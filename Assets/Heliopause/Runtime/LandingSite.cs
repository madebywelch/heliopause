using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Survey the same 4 m lattice the ship lands on. A new session chooses
    // another natural clearing without modifying the planet's elevation field.
    [AutoStaticsCleanup]
    public readonly partial struct LandingSite
    {
        public static LandingSite Current { get; private set; }
        static LandingSite[] crew;
        internal static LandingSite Host => crew == null ? Current : crew[0];
        internal static int ReservationEpoch { get; private set; }

        // The title has already streamed a solo clearing. Its rocks and
        // stems may now occupy a guest's hull even on the same terrain seed.
        static void Reserve(LandingSite[] sites)
        {
            if (crew == sites) return;
            crew = sites;
            ReservationEpoch++;
        }

        public readonly int World;
        readonly uint terrainSeed;
        public readonly double East, North;
        public readonly float Deck;
        public readonly Vector3 Normal;
        public double Latitude => East / OceanWorld.Radius;
        public double Longitude => North / OceanWorld.Radius;
        public Quaternion Pose => Quaternion.FromToRotation(Vector3.up, Normal);
        public bool Valid => Normal.y > 0 && World == OceanWorld.World && terrainSeed == OceanWorld.Seed(World);

        LandingSite(double east, double north, float deck, Vector3 normal)
        {
            World = OceanWorld.World;
            terrainSeed = OceanWorld.Seed(World);
            East = east;
            North = north;
            Deck = deck;
            Normal = normal;
        }

        // Only woody stems and exposed rock need to leave space for the hull,
        // the starboard ramp and a forward departure. Turf stays continuous.
        public static bool Clear(double east, double north, float radius)
        {
            if (!Current.Valid) return false;
            if (crew == null) return Current.Occupied(east, north, radius);
            foreach (var site in crew)
                if (site.Occupied(east, north, radius)) return true;
            return false;
        }

        bool Occupied(double east, double north, float radius)
        {
            double x = east - East, z = north - North;
            // The forward starboard view starts 7 m off axis at the nose.
            return x >= 0 && x <= 9 + radius && z >= 4 - radius && z <= 21 + radius
                || Math.Abs(x) <= 5 + radius && z >= -10 - radius && z <= 26 + radius
                || x >= 0 && x <= 11 + radius && Math.Abs(z + 3.32) <= 2.3 + radius;
        }

        static bool NearEdge(int n)
        {
            int offset = Math.Abs(n % IslandStream.Side);
            return offset <= IslandStream.ContactMargin || IslandStream.Side - offset <= IslandStream.ContactMargin;
        }

        public static LandingSite Find(uint sessionSeed)
        {
            var chosen = SurveyHome(sessionSeed);
            if (!chosen.Valid) throw new InvalidOperationException($"No safe landing on {OceanWorld.Name(OceanWorld.World)} for session {sessionSeed}.");
            Reserve(null);
            return Current = chosen;
        }

        static LandingSite SurveyHome(uint sessionSeed)
        {
            var chosen = default(LandingSite);
            float best = float.NegativeInfinity;
            static int Axis(uint n) => ((int)(n & 32767) - 16384) * OceanWorld.Spacing;

            // All candidates are in the sunlit equatorial sector at departure.
            // Leave a cell margin for the first synchronous collision mesh.
            for (int i = 0; i < 8192 && (i < 1536 || !chosen.Valid); i++)
            {
                uint h = OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)sessionSeed), i);
                int x = Axis(h), z = Axis(h >> 16);
                if (NearEdge(x) || NearEdge(z)) continue;
                float y = OceanWorld.Height(x, z);
                if (y < 3 || y > 27) continue;
                var ground = Habitat.Sample(x, z, y, Vector3.up);
                if (ground.Grass < .40f || ground.Soil < .45f) continue;
                if (!Survey(x, z, y, out var site, out float relief)) continue;

                // Prefer broad, walkable turf with forage near the bow and
                // an open sightline to water beyond it. Never require a beach.
                float score = ground.Grass - 4 * relief - 12 * Mathf.Sqrt(Mathf.Max(0, 1 - site.Normal.y * site.Normal.y));
                if (!OceanWorld.TryLand(x + 5.25, z - 3.32, out float exit, out var up) ||
                    Habitat.Sample(x + 5.25, z - 3.32, exit + LandingGear.Feet[0].y, up).Grass < .32f) continue;
                int dry = 0;
                for (int j = 0; j < 8; j++)
                {
                    double e = x + 32 * Math.Cos(j * Math.PI / 4);
                    double n = z + 32 * Math.Sin(j * Math.PI / 4);
                    if (!OceanWorld.TryLand(e, n, out float deck, out var normal) || deck < 2) continue;
                    dry++;
                    score += Habitat.Sample(e, n, deck + LandingGear.Feet[0].y, normal).Grass * .10f;
                }
                if (dry < 7 || OceanWorld.Height(x + 8, z + 24) < 2) continue;
                if (OceanWorld.Height(x, z + 64) < y && OceanWorld.Height(x, z + 160) < 0) score += .55f;
                if (score <= best) continue;
                chosen = site;
                best = score;
            }
            return chosen;
        }

        static bool Survey(int x, int z, float height, out LandingSite site, out float relief)
        {
            site = default;
            relief = 0;
            const int step = OceanWorld.Spacing;
            float dx = (OceanWorld.Height(x + step, z) - OceanWorld.Height(x - step, z)) / (2 * step);
            float dz = (OceanWorld.Height(x, z + step) - OceanWorld.Height(x, z - step)) / (2 * step);
            if (dx * dx + dz * dz > .0016f) return false;
            // The renderer interpolates these same vertices. Bounding every
            // corner also bounds the complete triangle under the keel and ramp.
            for (int j = -2; j <= 2; j++)
            for (int i = -1; i <= 1; i++)
            {
                float offset = OceanWorld.Height(x + i * step, z + j * step) - height;
                relief = Mathf.Max(relief, Mathf.Abs(offset - (dx * i + dz * j) * step));
                if (relief > .13f) return false;
            }
            if (Mathf.Abs(OceanWorld.Height(x + 8, z - 4) - height) > .48f) return false;
            var feet = LandingGear.Feet;
            Span<float> pad = stackalloc float[4];
            for (int i = 0; i < 4; i++)
                if (!OceanWorld.TryLand(x + feet[i].x, z + feet[i].z, out pad[i], out _)) return false;
            // Fit the loaded axle centres. Opposite struts take up the
            // remaining twist independently, as on a manual touchdown.
            float front = (pad[0] + pad[1]) * .5f, rear = (pad[2] + pad[3]) * .5f;
            dx = (pad[1] - pad[0] + pad[3] - pad[2]) / (2 * (feet[1].x - feet[0].x));
            dz = (front - rear) / (feet[0].z - feet[2].z);
            site = new LandingSite(x, z, front - feet[0].z * dz, new Vector3(-dx, 1, -dz).normalized);
            return true;
        }
    }
}
