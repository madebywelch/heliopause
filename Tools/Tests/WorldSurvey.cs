using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Copied into an isolated project by world-survey.sh. The survey uses the
    // live game sky, water, streamed terrain, precipitation and URP camera.
    [InitializeOnLoad]
    public static class WorldSurvey
    {
        const string Running = "Heliopause.WorldSurvey";
        static double Radius => OceanWorld.Radius;
        static Vector3 Sun => SolarSystem.AtWorld(OceanWorld.World,BinarySystem.Time).PlanetDirection;
        static string Folder => Environment.GetEnvironmentVariable("SURVEY_OUT");

        [Serializable]
        sealed class Catalog
        {
            public List<Sample> worlds = new();
        }

        [Serializable]
        sealed class Sample
        {
            public string id, name, globe, region, surface, flora;
            public bool playable;
            public int world;
            public uint seed;
            public double latitude, longitude, eastM, northM;
            public float cloudBaseM, atmosphereHeightM, windX, windZ, windSpeed, storm, precipitation;
            public float landFraction, seaThreshold, heightScale, terraceMix, strataStepM;
        }

        static WorldSurvey()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                Application.logMessageReceived += OnLog;
                var game = Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Survey(game));
            };
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type is not (LogType.Exception or LogType.Error or LogType.Assert)) return;
            // Unity 6000.7 may race its editor-only search index during batch startup.
            if (message.StartsWith("ArgumentOutOfRangeException:") && stack.Contains("UnityEditor.Search.SearchDatabase")
                && stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup")
                && !stack.Contains("Heliopause.")) return;
            Application.logMessageReceived -= OnLog;
            Debug.Log($"FAIL {message}\n{stack}");
            EditorApplication.Exit(1);
        }

        public static void Start()
        {
            if (!Application.isBatchMode || !Directory.Exists(Folder) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Use world-survey.sh with a graphics device.");
            SessionState.SetBool(Running, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Shipyard.Assemble();
            EditorApplication.EnterPlaymode();
        }

        static IEnumerable<(int world, uint seed)> Seeds()
        {
            string requested = Environment.GetEnvironmentVariable("SURVEY_SEEDS");
            if (!string.IsNullOrEmpty(requested))
            {
                foreach (string pair in requested.Split(' '))
                {
                    var values = pair.Split(':');
                    yield return (int.Parse(values[0], CultureInfo.InvariantCulture),
                        uint.Parse(values[1], CultureInfo.InvariantCulture));
                }
                yield break;
            }

            for (int i = 0; i < OceanWorld.PlanetCount; i++)
                yield return (i, OceanWorld.DefaultSeed(i));
            // A spread of sea levels, bed thicknesses, aerosol loads and humidities.
            uint[] varied = { 898631821, 2115825671, 2052421126, 2541784844, 4083484033,
                2056074554, 1449726070, 2315113675, 2230121904, 831249888 };
            for (int i = 0; i < varied.Length; i++) yield return (i % OceanWorld.PlanetCount, varied[i]);
        }

        // Fibonacci lattice, uniform in area rather than in latitude.
        static float LandFraction()
        {
            const int samples = 16384;
            int dry = 0;
            for (int i = 0; i < samples; i++)
            {
                double lat = Math.Asin((2d * i + 1) / samples - 1);
                double lon = i * 2.399963229728653 % (2 * Math.PI) - Math.PI;
                if (OceanWorld.Height(lat * Radius, lon * Radius) > -OpenOcean.Draft) dry++;
            }
            return (float)dry / samples;
        }

        static float Coast(Sample site)
        {
            var random = new System.Random(unchecked((int)site.seed));
            float best = float.NegativeInfinity, yaw = 0;
            Vector3 sunlight = Sun;
            for (int i = 0; i < 131072; i++)
            {
                double x = Math.Round((random.NextDouble() * .94 - .18) * Radius);
                double z = Math.Round((random.NextDouble() * 3.7 - 1.3) * Radius);
                var up = OceanWorld.Point(x / Radius, z / Radius) / (float)Radius + Vector3.up;
                float sun = Vector3.Dot(up, sunlight);
                if (sun < .39f || sun > .73f || OceanWorld.Height(x, z) is < -26 or > -1) continue;
                // Look along a shoreline. One side of the frame should show
                // exposed rock rising from the sea, the other an open channel.
                double a = random.NextDouble() * 2 * Math.PI;
                double dx = Math.Sin(a), dz = Math.Cos(a);
                float H(int ahead, int right) => OceanWorld.Height(x + dx * ahead + dz * right, z + dz * ahead - dx * right);
                int side = i % 2 == 0 ? 1 : -1;
                float headland = H(78, 27 * side);
                float channel = H(85, -33 * side);
                if (headland < 2 || channel > 0) continue;
                float cliff = H(44, 17 * side);
                float bay = H(48, -21 * side);
                // Prefer a visible cove and a second promontory over a single
                // sheer face filling the frame. Terraced beds can rise higher.
                float height = 10 + 12 * site.terraceMix;
                float score = -Math.Abs(headland - height) - Math.Abs(cliff - 3)
                    - .35f * Math.Abs(H(145, 34 * side) - height * 1.5f)
                    - .45f * Math.Abs(channel + 6) - .65f * Math.Abs(bay + 3)
                    - Math.Abs(H(62, 0) + 1) - Math.Abs(H(32, 0) + 2);
                if (score <= best) continue;
                best = score;
                site.eastM = x;
                site.northM = z;
                yaw = (float)a * Mathf.Rad2Deg;
            }
            if (!float.IsFinite(best)) throw new InvalidOperationException($"No coast found for seed {site.seed}");
            site.latitude = site.eastM / Radius * 180 / Math.PI;
            site.longitude = site.northM / Radius * 180 / Math.PI;
            return yaw;
        }

        static void Place(Expedition game, double east, double north, float altitude, int ticks = 1)
        {
            // Freeze flight while Weather performs its normal streaming work.
            game.Local.ManualEntry(east / Radius, north / Radius, altitude, Vector3.zero);
            // Zero skips simulation entirely. Advance by less than one microsecond
            // while the local mesh queue fills, independent of the host frame rate.
            for (int i = 0; i < ticks; i++) game.weather.Simulate(game, 1e-8f);
        }

        static void Render(Camera camera, string name, Quaternion view, float fov, int width = 1920, int height = 1080, Vector3? eye = null)
        {
            camera.transform.SetPositionAndRotation(eye ?? Vector3.up * 6, view);
            camera.fieldOfView = fov;
            camera.aspect = (float)width / height;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var active = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false, false);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                var raw = pixels.GetRawTextureData<byte>();
                int white = 0, magenta = 0, lit = 0;
                double sum = 0, squares = 0;
                for (int i = 0; i < raw.Length; i += 3)
                {
                    int r = raw[i], g = raw[i+1], b = raw[i+2];
                    if (r > 244 && g > 244 && b > 244) white++;
                    int luminance = (54 * r + 183 * g + 19 * b) >> 8;
                    if (luminance > 18) lit++;
                    sum += luminance;
                    squares += luminance * luminance;
                    if (r > 245 && g < 12 && b > 245) magenta++;
                }
                File.WriteAllBytes(Path.Combine(Folder, name), pixels.EncodeToPNG());
                int count = width * height;
                double contrast = Math.Sqrt(Math.Max(0, squares / count - (sum / count) * (sum / count)));
                if (white > count * .08 || contrast < 5 || magenta > count * .0003)
                    throw new InvalidOperationException($"{name} failed exposure check: white {white}, contrast {contrast:F1}, magenta {magenta}");
                // An 80% diameter disc covers half the frame, plus the atmosphere.
                if (width == height && (lit < count * .35 || lit > count * .70))
                    throw new InvalidOperationException($"{name} failed globe framing check: lit area {(float)lit / count:P1}");
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(pixels);
            }
        }

        static IEnumerator Capture(Expedition game, Sample site)
        {
            float yaw = Coast(site);
            var frame = new Orbit(site.northM / Radius, site.eastM / Radius);
            // The same departure disc used in warp, with the selected site
            // facing the camera. The angular diameter fills 80% of the frame.
            const float fov = 42;
            float alpha = Mathf.Atan(.8f * Mathf.Tan(.5f * fov * Mathf.Deg2Rad));
            float height = (float)Radius * (1 / Mathf.Sin(alpha) - 1);
            Place(game, site.eastM, site.northM, height);
            FlightScenery.Departure(Vector3.down, alpha * Mathf.Rad2Deg);
            Vector3 sun = frame.Local(Sun);
            float roll = Mathf.Atan2(sun.x, sun.z) * Mathf.Rad2Deg + 45;
            Render(game.eyes, site.globe, Quaternion.Euler(90, roll, 0), fov, 1440, 1440);

            // Begin the approach 0.145 radians back along a great circle,
            // keeping the exact same coastal site in the middle of the image.
            Vector3 up = frame.PlanetFrame(Vector3.up);
            Vector3 forward = frame.PlanetFrame(Quaternion.Euler(0, yaw, 0) * Vector3.forward);
            Vector3 eye = up * Mathf.Cos(.145f) - forward * Mathf.Sin(.145f);
            var orbit = new Orbit(Math.Atan2(eye.z, eye.y), Math.Asin(eye.x));
            Place(game, orbit.Latitude * Radius, orbit.Angle * Radius, (float)orbit.Altitude);
            Vector3 target = orbit.Local(up) - Vector3.up * (float)(1 + orbit.Altitude / Radius);
            Render(game.eyes, site.region, Quaternion.LookRotation(target), 40);

            // Outside the hull footprint the streamer publishes one cell
            // per tick. Let the entire 7 by 7 neighbourhood settle.
            // Keep the invisible ship's water reflection behind the camera.
            var coastEye = Quaternion.Euler(0, yaw, 0) * new Vector3(0, 6, 16);
            Place(game, site.eastM - coastEye.x, site.northM - coastEye.z, 4, 49);
            var air = game.weather.Airflow;
            site.cloudBaseM = air.CloudBase;
            site.windX = air.SurfaceWind.x;
            site.windZ = air.SurfaceWind.z;
            site.windSpeed = air.SurfaceWind.magnitude;
            site.storm = air.Storm;
            site.precipitation = air.Rain;
            Surface(game, site.seed, coastEye);
            Render(game.eyes, site.surface, Quaternion.Euler(4, yaw, 0), 43, eye: coastEye);
            // Instanced vegetation lives until frame end. Move the stream
            // only after the previous set of draw commands has expired.
            yield return null;
            PhotographShore(game, site, yaw);
        }

        static void Surface(Expedition game, uint seed, Vector3 eye)
        {
            game.eyes.transform.position = eye;
            var rain = game.weather.shower;
            if (rain.gameObject.activeSelf)
            {
                rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                rain.randomSeed = seed | 1u;
                rain.Simulate(.85f, true, true, false);
            }
            var field = game.weather.GetComponent<FloraField>();
            for (int i = 0; i < 40; i++) field.Refresh(false);
            field.Refresh(true);
            Physics.SyncTransforms();
        }

        // Walk in from the sea on the generated ground. Prefer a clear
        // sightline beside a tree, without planting anything for the camera.
        static void PhotographShore(Expedition game, Sample site, float yaw)
        {
            // A cove can be wider than the physical trunk range. Re-anchor
            // the grass and trunk grids on the nearest vegetated headland.
            var heading = Quaternion.Euler(0, yaw, 0);
            float best = float.NegativeInfinity, deck = 0;
            double east = site.eastM, north = site.northM;
            for (int ahead = 16; ahead <= 132; ahead += 4)
            for (int side = -56; side <= 56; side += 4)
            {
                var offset = heading * new Vector3(side, 0, ahead);
                double x = site.eastM + offset.x, z = site.northM + offset.z;
                if (!OceanWorld.TryFloor(x, z, out float ground) || ground < .7f ||
                    !OceanWorld.TryLand(x, z, out _, out var normal) || normal.y < .85f ||
                    OceanWorld.OverlapsRock(x, z, 1)) continue;
                var habitat = Habitat.Sample(x, z, ground, normal);
                float rank = habitat.Grass + .4f * habitat.Soil - .003f * offset.magnitude;
                if (habitat.Suitable(0)) rank += .55f;
                if (rank <= best) continue;
                best = rank;
                east = x;
                north = z;
                deck = ground + 6;
            }
            if (!float.IsFinite(best)) throw new InvalidOperationException($"No walkable shore near {site.id}");
            Place(game, east, north, deck, 12);
            var eye = Vector3.down * (6 - 1.48f);
            var target = eye + Quaternion.Euler(14, yaw, 0) * Vector3.forward;
            Surface(game, site.seed, eye);
            best = float.NegativeInfinity;
            var trunks = Object.FindObjectsByType<FloraTrunk>();
            foreach (var trunk in trunks)
            {
                Vector3 root = trunk.transform.position;
                if (root.sqrMagnitude > 50 * 50) continue;
                for (int i = 0; i < 12; i++)
                {
                    var facing = Quaternion.Euler(0, i * 30, 0) * Vector3.forward;
                    var from = root - facing * 9;
                    if (!OceanWorld.TryFloor(east + from.x, north + from.z, out float y) || y < .7f) continue;
                    from.y = y - deck + 1.48f;
                    if (Physics.CheckSphere(from, .45f)) continue;
                    var aim = root + Vector3.up * 2.4f + Vector3.Cross(Vector3.up,facing) * 2.7f;
                    if (Physics.Linecast(from,aim)) continue;
                    float score = 2 * trunk.transform.localScale.x - Mathf.Abs(from.y - root.y - 1.9f)
                        - .055f * from.magnitude - Mathf.Abs(Vector3.Dot(facing, game.weather.daylight.transform.forward) - .5f);
                    if (score <= best) continue;
                    best = score;
                    eye = from;
                    target = aim;
                }
            }
            Render(game.eyes, site.flora, Quaternion.LookRotation(target - eye), 54, eye: eye);

        }

        static IEnumerator Survey(Expedition game)
        {
            ShaderUtil.allowAsyncCompilation = false;
            Time.captureDeltaTime = 1f / 60;
            yield return null;
            // Compare every seed at the same wave phase and weather instant.
            Time.timeScale = 0;
            game.enabled = false;
            // Only the surface views should submit instanced vegetation.
            game.weather.GetComponent<FloraField>().enabled = false;
            game.eyes.enabled = false;
            game.GetComponent<Instruments>().enabled = false;
            game.StopTurn(Quaternion.identity);
            foreach (var root in new MonoBehaviour[] { game, game.weather })
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (!r.transform.IsChildOf(game.weather.shower.transform) && !r.transform.IsChildOf(game.weather.sea.transform))
                        r.forceRenderingOff = true;
            foreach (var light in game.weather.GetComponentsInChildren<Light>(true))
                if (light != game.weather.daylight) light.enabled = false;

            var catalog = new Catalog();
            foreach (var (world, seed) in Seeds())
            {
                OceanWorld.World = world;
                OceanWorld.SetPreviewSeed(world, seed);
                var geology = OceanWorld.Geology(world);
                bool playable = seed == OceanWorld.DefaultSeed(world);
                string name = OceanWorld.Name(world).ToLowerInvariant();
                string id = playable ? name : $"s{catalog.worlds.Count:D2}";
                var site = new Sample {
                    world = world, seed = OceanWorld.Seed(world), id = id, playable = playable,
                    name = char.ToUpperInvariant(name[0]) + name.Substring(1),
                    globe = id + "-globe.png", region = id + "-region.png", surface = id + "-surface.png", flora = id + "-flora.png",
                    landFraction = LandFraction(), atmosphereHeightM = Squall.AtmosphereTop,
                    seaThreshold = geology.x, heightScale = geology.y, terraceMix = geology.z, strataStepM = geology.w
                };
                yield return Capture(game, site);
                catalog.worlds.Add(site);
                OceanWorld.SetPreviewSeed(world, null);
                Debug.Log($"SURVEY {id} {world}:{seed} latitude {site.latitude:F4}, longitude {site.longitude:F4}, land {site.landFraction:P1}, rain {site.precipitation:P1}");
                yield return null;
            }

            string json = JsonUtility.ToJson(catalog, true);
            string template = File.ReadAllText(Environment.GetEnvironmentVariable("SURVEY_TEMPLATE"));
            const string key = "__SURVEY_DATA__";
            if (!template.Contains(key)) throw new InvalidDataException("Missing " + key + " in WorldSurvey.html");
            File.WriteAllText(Path.Combine(Folder, "survey.json"), json);
            File.WriteAllText(Path.Combine(Folder, "index.html"), template.Replace(key, json));
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(Running, false);
            Debug.Log("PASS world survey");
            EditorApplication.Exit(0);
        }
    }
}
