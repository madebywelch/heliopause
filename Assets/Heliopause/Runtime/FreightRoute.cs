using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static FreightRoute Freight { get; private set; } = null;

        internal static void UpdateFreight(FreightRoute route)
        {
            Freight = route;
            ReservationEpoch++;
        }
    }

    public sealed class FreightRoute : IDisposable
    {
        public const int Apron = 24;
        internal const double ApproachLead = 175000;
        // Shorter around a small body, where 175 km is a quarter of the way
        // to the horizon from orbit and the ship arrives much slower.
        internal static double LeadOn(int world) => OceanWorld.Parent(world) < 0 ? ApproachLead : 60000;
        static double Radius => OceanWorld.Radius;
        static double Circumference => 2 * Math.PI * Radius;
        // The active captain's orders come first. Other vessels contribute
        // physical stations, never routes, wallet entries or handling rights.
        internal readonly List<(double x,double z,Shipment job,string reservedFor)> Terminals = new();
        readonly List<(double x, double z, bool landing)> clearings = new(6);
        int world = -1;

        // High flight integrates a sphere. Close to the surface, scenery and
        // collision use metre offsets on an unscaled longitude grid.
        public static Vector2 Offset(Expedition game, double east, double north) =>
            Offset(OceanWorld.World, game.Latitude, game.SurfaceAngle, east, north);

        internal static Vector2 Offset(int world, double latitude, double longitude, double east, double north)
        {
            double Radius = OceanWorld.RadiusOf(world), Circumference = 2 * Math.PI * Radius;
            var grid = new Vector2((float)(east - latitude * Radius),
                (float)Math.IEEERemainder(north - longitude * Radius, Circumference));
            if (grid.sqrMagnitude <= 1000 * 1000) return grid;
            var sphere = Avionics.SiteVector(world, latitude, longitude, east / Radius, north / Radius);
            return Vector2.Lerp(grid, sphere, Mathf.InverseLerp(1000, 4000, grid.magnitude));
        }

        // Previewing a world must not change the selected order. Keep a
        // matching selection, then prefer a loaded consignment over a pickup.
        internal static Shipment ForWorld(CourierManifest manifest, int world)
        {
            if (manifest == null) return null;
            bool Deliver(Shipment s) => s?.Stowed == true && s.Destination == world;
            bool Collect(Shipment s) => s is { Stage: FreightStage.Pickup } && s.Origin == world;
            var selected = manifest.Focus;
            if (selected?.NextWorld == world) return selected;
            Shipment pickup = null;
            for (int i = 0; i < manifest.Capacity; i++)
            {
                var job = manifest[i];
                if (Deliver(job)) return job;
                if (Collect(job)) pickup ??= job;
            }
            return pickup;
        }

        internal static void FocusCourse(CourierManifest manifest, int world)
        {
            var job = ForWorld(manifest, world);
            if (job != null) manifest.Select(job.Slot);
        }

        // The windshield marker and the NAV computer share the same pin.
        // Walk to the counter once parked. Until then aim for its clear apron.
        public static bool Site(Expedition game, out double east, out double north, out string label)
        {
            east = north = 0;
            label = null;
            var job = game.Freight?.Focus;
            if (job == null || game.Route.Active || game.Route.Assisting) return false;
            if (job.Away)
            {
                // Fetching it comes before everything else on the order.
                (east, north, label) = (job.Spot.East, job.Spot.North, job.Kind == FreightKind.Pillow ? "TANK" : job.Stage == FreightStage.Ground ? "CASE" : "LEFT BEHIND");
                return job.Spot.World == OceanWorld.World && !job.Spot.Sunk;
            }
            // A case in hand or strapped down on its first leg belongs in the ship.
            if (job.NextWorld != OceanWorld.World || job.PickupLeg && job.Stage != FreightStage.Pickup) return false;
            bool pickup = job.PickupLeg;
            east = pickup ? job.PickupEast : job.DropEast;
            north = pickup ? job.PickupNorth : job.DropNorth;
            bool parked = game.FreightLanded && Offset(game, east, north).magnitude <= CourierManifest.Reach;
            if (!parked) east = pickup ? job.PickupLZEast : job.DropEast - Apron;
            label = pickup ? parked || !job.PickupApron ? "PICKUP" : "PICKUP LZ" : parked ? "DELIVERY" : "CARGO LZ";
            return true;
        }

        public static bool Approach(Expedition game, out Vector2 offset, out float pitch, out string label)
        {
            offset = Vector2.zero;
            pitch = 0;
            if (!Site(game, out double x, out double z, out label)) return false;
            offset = Offset(game, x, z);
            if (!game.FreightLanded && OceanWorld.TryLand(x, z, out float deck, out _))
                pitch = Mathf.Atan2(Mathf.Max(0, game.Altitude - deck), offset.magnitude) * Mathf.Rad2Deg;
            return true;
        }

#if UNITY_EDITOR || HELIOPAUSE_CREW_TEST
        public bool Prepare(Expedition game, Shipment job)
        {
            if (job == null || job.Origin != OceanWorld.World || (uint)job.Destination >= OceanWorld.WorldCount ||
                job.Origin == job.Destination || CourierManifest.ServiceBlock(game) != null) return false;
            var manifest = game.Freight;
            if (manifest == null) return false;
            bool shared = false, airborne = !game.FreightLanded;
            Shipment drop = null;
            for (int slot = 0; slot < manifest.Capacity; slot++)
            {
                var other = manifest[slot];
                if (other == null || other == job) continue;
                if (other.Destination == job.Destination) drop = other;
                bool origin = other.Origin == job.Origin;
                if (shared || !origin && other.Destination != job.Origin) continue;
                double x = origin ? other.PickupEast : other.DropEast, z = origin ? other.PickupNorth : other.DropNorth;
                bool apron = !origin || other.PickupApron;
                if (airborne ? !apron : Offset(game, x, z).magnitude > 50) continue;
                job.PickupEast = x;
                job.PickupNorth = z;
                job.PickupApron = apron;
                shared = true;
            }
            if (!shared)
            {
                job.PickupApron = airborne;
                if (airborne)
                {
                    if (!LocalPickup(game, job) &&
                        !Survey(job.Origin, game.weather.Airflow, out job.PickupEast, out job.PickupNorth)) return false;
                }
                else if (!Dispatch(game, job)) return false;
            }
            if (drop != null)
            {
                job.DropEast = drop.DropEast;
                job.DropNorth = drop.DropNorth;
                return true;
            }
            return Survey(job.Destination, game.weather.Airflow, out job.DropEast, out job.DropNorth);
        }

        static bool Dispatch(Expedition game, Shipment job)
        {
            double x = game.Latitude * Radius, z = game.SurfaceAngle * Radius;
            var yaw = Quaternion.Euler(0, game.Attitude.x, 0);
            // Prefer a short walk from the foot of the ramp. On a shoreline
            // search the rest of the bank before declining a collection.
            bool stern = game.CargoRamp!=null;
            for (int i = 0; i < 64; i++)
            {
                var point = i < 8 ? stern ? new Vector3(5.4f + i / 4 * 4, 0, -24.6f - i % 4 * 2) :
                    new Vector3(10.2f + i / 4 * 4, 0, -4.1f + i % 4 * 4) :
                    Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * ((stern?28:18) + .42f * (i - 8));
                if (job.Kind == FreightKind.Pillow) point.x = -point.x;
                point = yaw * point;
                double east = x + point.x, north = Math.IEEERemainder(z + point.z, Circumference);
                if (Math.Abs(east) >= Radius * Math.PI * .5 || !Footing(job.Origin, east, north)) continue;
                if (OceanWorld.OverlapsRock(east, north, 1.5f)) continue;
                job.PickupEast = east;
                job.PickupNorth = north;
                return true;
            }
            return false;
        }

#endif
        static bool Footing(int world, double east, double north)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int i = -2; i <= 2; i += 2)
            for (int j = -2; j <= 2; j += 2)
            {
                if (!OceanWorld.TryLand(world, east + i, north + j, out float deck, out _)) return false;
                float height = deck + LandingGear.Feet[0].y;
                lo = Mathf.Min(lo, height);
                hi = Mathf.Max(hi, height);
                if (lo < 1 || hi - lo > .25f) return false;
            }
            return true;
        }

#if UNITY_EDITOR || HELIOPAUSE_CREW_TEST
        // Lead the descent along the current track. A low hover should find a
        // nearby clearing, not a terminal on the opposite side of the world.
        static bool LocalPickup(Expedition game, Shipment job)
        {
            var v = game.InOrbit ? game.Path.LocalVelocity : game.Local.Velocity;
            var track = new Vector2(v.x, v.z);
            float lead = Mathf.Min((float)LeadOn(job.Origin), Mathf.Min(1.2f * game.Altitude, track.magnitude * 110));
            var ahead = track.normalized * lead;
            double east = game.Latitude * Radius + ahead.x;
            double north = game.SurfaceAngle * Radius + ahead.y / Math.Max(.1, Math.Cos(game.Latitude));
            if (!Nearest(job.Origin, ref east, ref north)) return false;
            job.PickupEast = east + Apron;
            job.PickupNorth = north;
            return true;
        }

#endif
        // The closest place to set down with room for a terminal beside it.
        internal static bool Nearest(int world, ref double east, ref double north)
        {
            double circumference = 2 * Math.PI * OceanWorld.RadiusOf(world);
            const int step = OceanWorld.Spacing;
            for (int i = 0; i < 1536; i++)
            {
                // A golden-angle spiral grows from tens of metres to 60 km.
                double range = 48 + i * (1 + .025 * i);
                double angle = i * 2.39996323;
                int x = (int)Math.Round((east + Math.Cos(angle) * range) / step) * step;
                double z0 = Math.IEEERemainder(north + Math.Sin(angle) * range, circumference);
                int z = (int)Math.Round(z0 / step) * step;
                if (!ApronFits(world, x, z)) continue;
                (east, north) = (x, z);
                return true;
            }
            return false;
        }

        // Check the actual shoe contacts, ramp and terminal independently.
        static bool ApronFits(int world, int x, int z)
        {
            const int step = OceanWorld.Spacing;
            double size = OceanWorld.RadiusOf(world) * Math.PI;
            if (Math.Abs(x) > size * .5 - 256) return false;
            if (LandingSite.NearEdge(x) || LandingSite.NearEdge(z) || Math.Abs(z) > size - 256) return false;
            float h = OceanWorld.IntactHeight(world, x, z, 0);
            if (h < 3 || !LandingSite.Survey(world, x, z, h, out _, out _)) return false;
            if (ImpactField.Intersects(world, x - 20, z - 20, x + Apron + 4, z + 20)) return false;
            if (!Footing(world, x + Apron, z)) return false;
            for (int e = step; e <= Apron; e += step)
            for (int n = -step; n <= step; n += step)
            {
                float y = OceanWorld.IntactHeight(world, x + e, z + n, 0);
                if (y < 2 || Math.Abs(y - h) > .9f) return false;
            }
            return true;
        }

        internal static bool Survey(int world, Squall air, out double east, out double north)
        {
            east = north = 0;
            // The destination need not be the world underfoot.
            double Radius = OceanWorld.RadiusOf(world), Circumference = 2 * Math.PI * Radius;
            double epoch = BinarySystem.Time;
            var sun = WorldClimate.Reception(world, epoch);
            int cx = (int)(.48 * Radius * Math.Asin(sun.x)), cz = (int)(Radius * Math.Atan2(sun.z, sun.y));
            int tested = 0;
            bool shaded = false;
            float best = float.NegativeInfinity;
            const int step = OceanWorld.Spacing;
            for (int i = 0; i < 8192 && tested < 48; i++)
            {
                uint seed = OceanWorld.SiteSeed(world, cx, i);
                // Give eclipsed sectors and unusually dry weather a wider
                // search, without losing the near-equatorial approach.
                bool wide = i % 4 == 3;
                int x = (cx / step + ((int)(seed & 65535) - 32768) * (wide ? 5 : 1)) * step;
                int z = (cz / step + ((int)(seed >> 16) - 32768) * (wide ? 11 : 1)) * step;
                z = (int)(Math.IEEERemainder(z, Circumference) / step) * step;
                var light = SolarSystem.Surface(world, x / Radius, z / Radius, 0, epoch + 300);
                if (light.Direction.y < .25f) continue;
                bool lit = light.Visibility >= .99f && DayArrival(world, x, z, epoch + 120) && DayArrival(world, x, z, epoch + 300);
                if (!lit && shaded || !ApronFits(world, x, z)) continue;
                // The shadow of a wider neighbour covers a whole world for more
                // than an hour. Keep a place on its day side for such a time.
                if (!lit)
                {
                    shaded = true;
                    (east, north) = (x + Apron, z);
                    continue;
                }
                tested++;
                float score = world == OchreStorms.World ? FrontScore(air, (x + Apron) / Radius, z / Radius) : 1;
                if (score <= best) continue;
                best = score;
                east = x + Apron;
                north = z;
                if (best > .8f) break;
            }
            return tested > 0 || shaded;
        }

        // Route a recorder through an existing front near expected arrival.
        // Waiting changes exposure on the same clock the WX chart samples.
        static float FrontScore(Squall air, double latitude, double longitude)
        {
            Squall.FrontReading Front(float seconds) => air.FrontOn(OchreStorms.World, latitude, longitude, seconds);
            float peak = Front(300).Rain;
            float rain = .25f * Front(240).Rain + .5f * peak + .25f * Front(360).Rain;
            if (peak > .35f && NextGap(air, OchreStorms.World, latitude, longitude, 300) > 0)
                return rain + .4f;
            return rain * .8f;
        }

        internal static int NextGap(Squall air, int world, double latitude, double longitude, int start = 0)
        {
            for (int t = start + 30; t <= start + 300; t += 30)
                if (air.FrontOn(world, latitude, longitude, t).Warning.Length == 0 &&
                    air.FrontOn(world, latitude, longitude, t + 15).Warning.Length == 0) return t;
            return 0;
        }

        // A known terminal stays fixed even if the player waits until night.
        // Transfer still tests the approach lane for planets and the star.
        internal static bool Insertion(Shipment job, int world, out double3 radial)
        {
            radial = default;
            if (job == null) return false;
            if (job.Away) return job.Spot.World == world && !job.Spot.Sunk && Capture(world, job.Spot.East, job.Spot.North, out radial);
            if (job.Stage == FreightStage.Pickup && job.Origin == world)
                return Capture(world, job.PickupLZEast, job.PickupNorth, out radial);
            return job.Stowed && job.Destination == world &&
                Capture(world, job.DropEast - Apron, job.DropNorth, out radial);
        }

        // A circular capture starts northbound, or southbound at a satellite. Solve the inverse great-circle
        // step to put the landing area ahead of the bow, a manual dive away.
        internal static bool Capture(int world, double east, double north, out double3 radial)
        {
            radial = default;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            double Radius = OceanWorld.RadiusOf(world), arc = LeadOn(world) / Radius;
            double latitude = east / Radius, angle = north / Radius;
            double x = Math.Sin(latitude) / Math.Cos(arc);
            // A polar pickup can lie beyond the maximum latitude reached
            // on a prograde pass. Approach along its meridian instead.
            if (Math.Abs(x) > .94) x = Math.Sin(latitude - Math.Sign(latitude) * arc);
            else angle -= (OceanWorld.Parent(world) < 0 ? 1 : -1) * Math.Atan2(Math.Sin(arc), Math.Sqrt(1 - x * x) * Math.Cos(arc));
            double c = Math.Sqrt(1 - x * x);
            radial = new double3(x, c * Math.Cos(angle), c * Math.Sin(angle));
            return true;
        }

        static bool DayArrival(int world, double east, double north, double epoch)
        {
            if (!Capture(world, east, north, out var r)) return false;
            var light = SolarSystem.Surface(world, Math.Asin(r.x), Math.Atan2(r.z, r.y), 0, epoch + 70);
            return light.Direction.y > .1f && light.Visibility > .99f;
        }

        public void Tick(Expedition game, float dt)
        {
            var manifest = game.Freight;
            game.Route.Freight = manifest;
            Terminals.Clear();
            if (world != OceanWorld.World)
            {
                world = OceanWorld.World;
                clearings.Clear();
            }
            bool changed = Include(manifest, null);
            var crew = game.Crew;
            if (crew?.Active == true)
            {
                foreach (var pilot in crew.Pilots)
                {
                    if (pilot.Peer == crew.Me.Aboard) continue;
                    // A passenger's own ship remains parked. The host has no
                    // mirror for itself, and a client may have a stale echo.
                    var ledger = pilot.Peer == crew.LocalPeer ? game.Manifest : pilot.Mirror;
                    changed |= Include(ledger, pilot.Name);
                }
                // Retain a completed apron while the cabinet is still under
                // someone's boots. Discard distant, no longer advertised pins.
                for (int i = clearings.Count - 1; i >= 0; i--)
                {
                    var (x, z, _) = clearings[i];
                    if (Active(x,z) || game.Depot.HasSite(x,z)) continue;
                    clearings.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) LandingSite.UpdateFreight(this);
        }

        bool Active(double x, double z)
        {
            foreach (var pin in Terminals)
                if (pin.x == x && pin.z == z) return true;
            return false;
        }

        bool Include(CourierManifest manifest, string reservedFor)
        {
            if (manifest == null) return false;
            bool changed = false;
            for (int slot = 0; slot < manifest.Capacity; slot++)
            {
                var job = manifest[slot];
                if (job == null) continue;
                bool drop = job.Destination == world;
                if (!drop && job.Origin != world) continue;
                var site = drop ? (job.DropEast, job.DropNorth, true) : (job.PickupEast, job.PickupNorth, job.PickupApron);
                Terminals.Add((site.Item1,site.Item2,job,reservedFor));
                if (clearings.Contains(site)) continue;
                clearings.Add(site);
                changed = true;
            }
            return changed;
        }

        // Keep completed sites clear until departure. Restoring trees and rock
        // under a parked hull when the player collects payment would trap it.
        internal bool Clear(double east, double north, float radius)
        {
            if (world != OceanWorld.World) return false;
            foreach (var (x, z, landing) in clearings)
                if (Covers(x, z, landing, east, north, radius)) return true;
            return false;
        }

        internal static bool Covers(double x, double z, bool landing, double east, double north, float radius)
        {
            double dx = east - x, dz = Math.Abs(north - z);
            if (dz > Circumference * .5) dz = Math.Abs(Math.IEEERemainder(dz, Circumference));
            if (Math.Abs(dx) <= 6 + radius && dz <= 6 + radius) return true;
            // Leave the rear ramp and its runout clear on any heading.
            return landing && (dx + Apron)*(dx + Apron) + dz*dz <= (27.5 + radius)*(27.5 + radius);
        }

        internal void Claim(List<(double, double, bool)> into)
        {
            if (world == OceanWorld.World) into.AddRange(clearings);
        }

        public void Dispose()
        {
            Terminals.Clear();
            clearings.Clear();
            if (LandingSite.Freight == this) LandingSite.UpdateFreight(null);
        }
    }
}
