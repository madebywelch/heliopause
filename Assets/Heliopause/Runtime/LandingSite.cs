using System;
using System.Collections.Generic;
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
            Berths = sites == null ? Array.Empty<Vector2Int>() : Array.ConvertAll(sites, site => new Vector2Int((int)site.East, (int)site.North));
            ReservationEpoch++;
        }

        public readonly int World;
        readonly ulong terrainSeed;
        internal static void ForgetTerrain()
        {
            Current = default;
            Reserve(null);
            ReservationEpoch++;
        }
        public readonly double East, North;
        public readonly float Deck;
        public readonly Vector3 Normal;
        readonly Vector2 forward;
        public double Latitude => East / OceanWorld.RadiusOf(World);
        public double Longitude => North / OceanWorld.RadiusOf(World);
        public Quaternion Pose => Quaternion.FromToRotation(Vector3.up, Normal);
        public bool Valid => ValidFor(OceanWorld.World);
        bool ValidFor(int world) => Normal.y > 0 && World == world && terrainSeed == OceanWorld.GroundKey(World);

        LandingSite(int world, double east, double north, float deck, Vector3 normal, Vector3 heading=default)
        {
            World = world;
            terrainSeed = OceanWorld.GroundKey(World);
            East = east;
            North = north;
            Deck = deck;
            Normal = normal;
            forward = new Vector2(heading.x,heading.z).normalized;
            if(forward==Vector2.zero) forward=Vector2.up;
        }

        // Only woody stems and exposed rock need to leave space for the hull,
        // the starboard ramp and a forward departure. Turf stays continuous.
        public static bool Clear(double east, double north, float radius) => Clear(OceanWorld.World, east, north, radius);

        internal static bool Clear(int world, double east, double north, float radius)
        {
            if (world == 0 && Strata.BaySchist && SchistClearing(east, north, radius)) return true;
            // What stood beside a home when it was built still stands on return.
            if (Homes.Occupied(world, east, north, Mathf.Min(radius, .25f))) return true;
            // A listener reserves the crew berths without choosing a local pilot.
            if (!Host.ValidFor(world)) return false;
            if (crew == null) return Current.Occupied(east, north, radius);
            foreach (var site in crew)
                if (site.Occupied(east, north, radius)) return true;
            return false;
        }

        // The claims on the ground around one place, as they are now. A thread that
        // sets rocks reads this copy while the flight goes on. Any change to them
        // raises the epoch, and the tile is built again.
        internal sealed class Claims
        {
            internal LandingSite[] berths;
            internal bool schist;
            internal readonly List<HomeSite> homes = new();

            internal bool AtHome(double east, double north, float radius)
            {
                foreach (var home in homes)
                    if (home.KeepsClear(east, north, radius)) return true;
                return false;
            }

            internal bool Clear(double east, double north, float radius)
            {
                if (AtHome(east, north, radius)) return true;
                if (schist && SchistClearing(east, north, radius, rocks:true)) return true;
                foreach (var home in homes)
                    if (home.Covers(east, north, Mathf.Min(radius, .25f))) return true;
                foreach (var berth in berths)
                    if (berth.Occupied(east, north, radius)) return true;
                return false;
            }
        }

        internal static Claims Near(int world, double east, double north, float range)
        {
            // A home reaches a good way from its anchor, and its rock lies close to it.
            List<HomeSite> homes = null;
            if (Homes.Ledger != null)
                foreach (var site in Homes.Ledger.Sites)
                    if (Around(world, site, east, north, range)) (homes ??= new()).Add(site);
            if (homes == null && !Clear(world, east, north, range)) return null;
            var claims = new Claims { schist = world == 0 && Strata.BaySchist, berths = !Host.ValidFor(world) ? Array.Empty<LandingSite>() : crew ?? new[] { Current } };
            if (homes != null) claims.homes.AddRange(homes);
            return claims;
        }

        static bool Around(int world, HomeSite site, double east, double north, float range) => site.Anchor.World == world &&
            Math.Abs(site.Anchor.East - east) < 140 + range && Math.Abs(ImpactField.Wrap(world, site.Anchor.North - north)) < 140 + range;

        bool Occupied(double east, double north, float radius)
        {
            double dx=east-East, dz=north-North;
            dz=ImpactField.Wrap(World,dz);
            // A resumed mooring can point in any direction. Reserve both
            // ramps in deck space, including the runout beyond the toe.
            double x=dx*forward.y-dz*forward.x, z=dx*forward.x+dz*forward.y;
            if(Kestrel.Active)
            {
                // Keep the approach to the forequarter clear of rock and woody
                // crowns. The title camera looks back down this same lane.
                double edge=6.45+Math.Max(0,Math.Min(10,(z+5)*.55));
                return x >= -6.45-radius && x <= edge+radius && z >= -14.1-radius && z <= 29+radius
                    || Math.Abs(x)<=7.50+radius && z>=-13-radius && z<=-5+radius
                    || Math.Abs(x)<=3.05+radius && z>=-27.5-radius && z<=-12+radius
                    || x >= 0 && x <= 11+radius && Math.Abs(z+4.1)<=2.5+radius;
            }
            // The forward starboard view starts 7 m off axis at the nose.
            return x >= 0 && x <= 9 + radius && z >= 4 - radius && z <= 21 + radius
                || Math.Abs(x) <= 5 + radius && z >= -10 - radius && z <= 26 + radius
                || x >= 0 && x <= 11 + radius && Math.Abs(z + 3.32) <= 2.3 + radius;
        }

        internal static bool NearEdge(int n)
        {
            int offset = Math.Abs(n % IslandStream.Side);
            return offset <= IslandStream.ContactMargin || IslandStream.Side - offset <= IslandStream.ContactMargin;
        }

        public static LandingSite Find(uint sessionSeed)
        {
            var chosen = sessionSeed == First && ReliefMap.Revision <= 3 && Beginning(out var beginning) ? beginning : SurveyHome(sessionSeed);
            if (!chosen.Valid) throw new InvalidOperationException($"No safe landing on {OceanWorld.Name(OceanWorld.World)} for session {sessionSeed}.");
            Reserve(null);
            return Current = chosen;
        }

        // A preview only. Saved terrain and explicit First replays keep their
        // original paths. The index order is shuffled when the list is baked.
        internal static bool Varied => Environment.GetEnvironmentVariable("HELIOPAUSE_VARIED_LANDINGS") == "1";
        internal static int PreviewTerrain => ReliefMap.Crags;
        internal static ReadOnlySpan<(int x, int z)> Clearings =>
            OceanWorld.World == 0 && ReliefMap.SurfaceRevision == PlacesRevision ? places : default;

        static int Axis(uint n) => ((int)(n & 32767) - 16384) * OceanWorld.Spacing;

        // The same safety check at bake time and at touchdown. Survey checks
        // the gear and keel. Occupied reserves the hull and runout when streamed.
        internal static bool Fits(int x, int z, out LandingSite site)
        {
            site = default;
            if (NearEdge(x) || NearEdge(z)) return false;
            float y = OceanWorld.Height(x,z);
            return y >= 1 && Survey(x,z,y,out site,out _) &&
                OceanWorld.TryLand(x+7.2,z-4.1,out float deck,out var up) &&
                deck + LandingGear.Feet[0].y > 0 && up.y >= .965f;
        }

        static LandingSite SurveyHome(uint sessionSeed)
        {
            if (OceanWorld.World == 0 && ReliefMap.SurfaceRevision == PlacesRevision && Varied &&
                (sessionSeed != First || ReliefMap.Revision > 3))
            {
                int start = (int)(unchecked(sessionSeed - 1u) % (uint)places.Length);
                for (int i = 0; i < places.Length; i++)
                {
                    var (x, z) = places[(start + i) % places.Length];
                    if (Fits(x, z, out var berth)) return berth;
                }
            }
            if (OceanWorld.Highland(OceanWorld.World))
            {
                var coast = SurveyCoast(sessionSeed);
                if (coast.Valid) return ReliefMap.Revision is 2 or 3 ? StarterShore(coast, sessionSeed) : coast;
            }
            var chosen = default(LandingSite);
            float best = float.NegativeInfinity;

            // All candidates are in the sunlit equatorial sector at departure.
            // Leave a cell margin for the first synchronous collision mesh.
            for (int i = 0; i < 8192 && (i < 1536 || !chosen.Valid); i++)
            {
                uint h = OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)sessionSeed), i);
                if (!Appraise(Axis(h), Axis(h >> 16), out var site, out float score)) continue;
                Shortlist(in site, score);
                if (score <= best) continue;
                chosen = site;
                best = score;
            }
            return NearLife(chosen,sessionSeed);
        }

        // Everything a first landing asks of a clearing, and how good it is.
        static bool Appraise(int x, int z, out LandingSite site, out float score)
        {
            site = default;
            score = 0;
            if (NearEdge(x) || NearEdge(z)) return false;
            float y = OceanWorld.Height(x, z);
            if (y < 3 || y > 27) return false;
            var ground = Habitat.Sample(x, z, y, Vector3.up);
            if (ground.Fertile < .40f || ground.Soil < .45f) return false;
            if (!Survey(x, z, y, out site, out float relief)) return false;

            // Prefer broad, walkable turf with forage near the bow and
            // an open sightline to water beyond it. Never require a beach.
            score = ground.Fertile - 4 * relief - 12 * Mathf.Sqrt(Mathf.Max(0, 1 - site.Normal.y * site.Normal.y));
            double toeX=x+(Kestrel.Active?7.2:5.25), toeZ=z-(Kestrel.Active?4.1:3.32);
            if (!OceanWorld.TryLand(toeX,toeZ,out float exit,out var up) ||
                Habitat.Sample(toeX,toeZ,exit + LandingGear.Feet[0].y,up).Fertile < .32f) return false;
            int dry = 0;
            for (int j = 0; j < 8; j++)
            {
                double e = x + 32 * Math.Cos(j * Math.PI / 4);
                double n = z + 32 * Math.Sin(j * Math.PI / 4);
                if (!OceanWorld.TryLand(e, n, out float deck, out var normal) || deck < 2) continue;
                dry++;
                score += Habitat.Sample(e, n, deck + LandingGear.Feet[0].y, normal).Fertile * .10f;
            }
            if (dry < 7 || OceanWorld.Height(x + 8, z + 24) < 2) return false;
            if (OceanWorld.Height(x, z + 64) < y && OceanWorld.Height(x, z + 160) < 0) score += .55f;
            return true;
        }

        static bool Survey(int x, int z, float height, out LandingSite site, out float relief) =>
            Survey(OceanWorld.World, x, z, height, out site, out relief);

        internal static bool Survey(int world, int x, int z, float height, out LandingSite site, out float relief)
        {
            float Sample(int east, int north) => world == OceanWorld.World ? OceanWorld.Height(east, north)
                : OceanWorld.IntactHeight(world, east, north, 0);
            site = default;
            relief = 0;
            const int step = OceanWorld.Spacing;
            float dx = (Sample(x + step, z) - Sample(x - step, z)) / (2 * step);
            float dz = (Sample(x, z + step) - Sample(x, z - step)) / (2 * step);
            if (dx * dx + dz * dz > .0016f) return false;
            // The renderer interpolates these same vertices. Bounding every
            // corner also bounds the complete triangle under the keel and ramp.
            for (int j = -2; j <= 2; j++)
            for (int i = -1; i <= 1; i++)
            {
                float offset = Sample(x + i * step, z + j * step) - height;
                relief = Mathf.Max(relief, Mathf.Abs(offset - (dx * i + dz * j) * step));
                if (relief > .13f) return false;
            }
            if (Mathf.Abs(Sample(x + 8, z - 4) - height) > .48f) return false;
            // Crews share their clearings, so every class looks with the footprint of
            // the cutters. Only the height of the deck is a ship's own.
            var feet = Fleet.Active.Gear != null ? KestrelGear.Feet : LandingGear.Feet;
            float sole = LandingGear.Feet[0].y;
            Span<float> pad = stackalloc float[4];
            for (int i = 0; i < 4; i++)
                if (!OceanWorld.TryLand(world, x + feet[i].x, z + feet[i].z, out pad[i], out _)) return false;
            // Fit the loaded axle centres. Opposite struts take up the
            // remaining twist independently, as on a manual touchdown.
            float front = (pad[0] + pad[1]) * .5f, rear = (pad[2] + pad[3]) * .5f;
            float fore=feet[1].x-feet[0].x, aft=feet[3].x-feet[2].x;
            dx = Kestrel.Active ? ((pad[1]-pad[0])*fore+(pad[3]-pad[2])*aft)/(fore*fore+aft*aft)
                : (pad[1]-pad[0]+pad[3]-pad[2])/(2*fore);
            dz = (front - rear) / (feet[0].z - feet[2].z);
            float datum=front-feet[0].z*dz;
            if(Kestrel.Active)
            {
                // A longer keel reaches the next terrain cell at each end.
                // Reject diagonal twist outside the independently loaded shoes.
                for(int i=0;i<feet.Length;i++)
                {
                    float error=Mathf.Abs(pad[i]-datum-feet[i].x*dx-feet[i].z*dz);
                    if(error>.038f) return false;
                }
                for(int j=-3;j<=4;j++)
                for(int i=-2;i<=2;i++)
                {
                    float bed=Sample(x+i*step,z+j*step);
                    float plane=datum+sole+(dx*i+dz*j)*step;
                    float error=Mathf.Abs(bed-plane);
                    if(error>.5f || bed<0 || (i==2 && j==-1 && error>.18f)) return false;
                    relief=Mathf.Max(relief,.32f*error);
                }
                // Use the same search on both rigs so mixed crews get the
                // same sites. Check the aft keel and ramp to the next vertex
                // beyond the fully extended toe without penalizing the score.
                for(int j=-4;j>=-7;j--)
                for(int i=-1;i<=1;i++)
                {
                    float bed=Sample(x+i*step,z+j*step);
                    float plane=datum+sole+(dx*i+dz*j)*step;
                    if(bed<0 || Mathf.Abs(bed-plane)>.50f) return false;
                }
                datum-=sole*(Mathf.Sqrt(1+dx*dx+dz*dz)-1);
            }
            site = new LandingSite(world, x, z, datum, new Vector3(-dx, 1, -dz).normalized);
            return true;
        }
    }
}
