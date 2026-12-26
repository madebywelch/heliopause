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
        const double Radius = OceanWorld.Radius;
        const double Circumference = 2 * Math.PI * Radius;
        readonly List<(double x, double z, bool landing)> clearings = new(6);
        int world = -1;

        // High flight integrates a sphere. Close to the surface, scenery and
        // collision use metre offsets on an unscaled longitude grid.
        public static Vector2 Offset(Expedition game, double east, double north) =>
            Offset(game.Latitude, game.SurfaceAngle, east, north);

        internal static Vector2 Offset(double latitude, double longitude, double east, double north)
        {
            var grid = new Vector2((float)(east - latitude * Radius),
                (float)Math.IEEERemainder(north - longitude * Radius, Circumference));
            if (grid.sqrMagnitude <= 1000 * 1000) return grid;
            var sphere = Avionics.SiteVector(latitude, longitude, east / Radius, north / Radius);
            return Vector2.Lerp(grid, sphere, Mathf.InverseLerp(1000, 4000, grid.magnitude));
        }

        // Previewing a world must not change the selected rack. Keep a
        // matching selection, then prefer a loaded consignment over a pickup.
        internal static Shipment ForWorld(CourierManifest manifest, int world)
        {
            if (manifest == null) return null;
            bool Deliver(Shipment s) => s is { Stage: FreightStage.Secured } && s.Destination == world;
            bool Collect(Shipment s) => s is { Stage: FreightStage.Pickup } && s.Origin == world;
            var selected = manifest.Focus;
            if (Deliver(selected) || Collect(selected)) return selected;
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

        public static bool Approach(Expedition game, out Vector2 offset, out float pitch, out string label)
        {
            offset = Vector2.zero;
            pitch = 0;
            label = null;
            var job = game.Freight?.Focus;
            if (job == null || game.Route.Active || game.Route.Assisting) return false;
            bool pickup = job.Stage == FreightStage.Pickup;
            if ((pickup ? job.Origin : job.Destination) != OceanWorld.World) return false;
            double x = pickup ? job.PickupEast : job.DropEast, z = pickup ? job.PickupNorth : job.DropNorth;
            offset = Offset(game, x, z);
            bool parked = game.FreightLanded && offset.magnitude <= CourierManifest.Reach;
            if (!pickup && !parked)
            {
                x -= Apron;
                offset = Offset(game, x, z);
            }
            label = pickup ? "PICKUP" : parked ? "DEPOT" : "CARGO LZ";
            if (!parked && OceanWorld.TryLand(x, z, out float deck, out _))
                pitch = Mathf.Atan2(Mathf.Max(0, game.Altitude - deck), offset.magnitude) * Mathf.Rad2Deg;
            return true;
        }

        public bool Prepare(Expedition game, Shipment job)
        {
            if (job == null || job.Origin != OceanWorld.World || (uint)job.Destination >= OceanWorld.WorldCount ||
                job.Origin == job.Destination || !game.FreightLanded) return false;
            var manifest = game.Freight;
            if (manifest == null) return false;
            bool shared = false;
            Shipment drop = null;
            for (int slot = 0; slot < manifest.Capacity; slot++)
            {
                var other = manifest[slot];
                if (other == null || other == job) continue;
                if (other.Destination == job.Destination) drop = other;
                bool origin = other.Origin == job.Origin;
                if (shared || !origin && other.Destination != job.Origin) continue;
                double x = origin ? other.PickupEast : other.DropEast, z = origin ? other.PickupNorth : other.DropNorth;
                if (Offset(game, x, z).magnitude > 50) continue;
                job.PickupEast = x;
                job.PickupNorth = z;
                shared = true;
            }
            if (!shared && !Dispatch(game, job)) return false;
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
            for (int i = 0; i < 64; i++)
            {
                var point = i < 8 ? new Vector3(10.2f + i / 4 * 4, 0, -4.1f + i % 4 * 4) :
                    Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (18 + .42f * (i - 8));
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

        // Pick a natural clearing on the day side. Check the actual four shoe
        // contacts, bridge to the ramp and terminal foundation independently.
        internal static bool Survey(int world, Squall air, out double east, out double north)
        {
            east = north = 0;
            double epoch = BinarySystem.Time;
            var sun = math.normalize(SolarSystem.Centre(epoch) - BinarySystem.Centre(world, epoch));
            int cx = (int)(.48 * Radius * Math.Asin(sun.x)), cz = (int)(Radius * Math.Atan2(sun.z, sun.y));
            int tested = 0;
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
                if (LandingSite.NearEdge(x) || LandingSite.NearEdge(z) || Math.Abs(z) > Circumference * .5 - 256) continue;
                float h = OceanWorld.IntactHeight(world, x, z, 0);
                if (h < 3 || !LandingSite.Survey(world, x, z, h, out _, out _)) continue;
                if (ImpactField.Intersects(world, x - 20, z - 20, x + Apron + 4, z + 20)) continue;
                if (!Footing(world, x + Apron, z)) continue;
                bool accessible = true;
                for (int e = step; e <= Apron; e += step)
                for (int n = -step; n <= step; n += step)
                {
                    float y = OceanWorld.IntactHeight(world, x + e, z + n, 0);
                    if (y < 2 || Math.Abs(y - h) > .9f) accessible = false;
                }
                if (!accessible) continue;
                var light = SolarSystem.Surface(world, x / Radius, z / Radius, 0, epoch + 300);
                if (light.Direction.y < .25f || light.Visibility < .99f ||
                    !DayArrival(world, x, z, epoch + 120) || !DayArrival(world, x, z, epoch + 300)) continue;
                tested++;
                float score = world == OchreStorms.World ? FrontScore(air, (x + Apron) / Radius, z / Radius) : 1;
                if (score <= best) continue;
                best = score;
                east = x + Apron;
                north = z;
                if (best > .8f) break;
            }
            return tested > 0;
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
            if (job.Stage == FreightStage.Pickup && job.Origin == world)
                return Capture(job.PickupEast, job.PickupNorth, out radial);
            return job.Stage == FreightStage.Secured && job.Destination == world &&
                Capture(job.DropEast - Apron, job.DropNorth, out radial);
        }

        // A circular capture starts prograde. Solve the inverse great-circle
        // step to put the landing area ahead of the bow, a manual dive away.
        static bool Capture(double east, double north, out double3 radial)
        {
            radial = default;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            const double arc = 175000 / Radius;
            double latitude = east / Radius, angle = north / Radius;
            double x = Math.Sin(latitude) / Math.Cos(arc);
            // A polar pickup can lie beyond the maximum latitude reached
            // on a prograde pass. Approach along its meridian instead.
            if (Math.Abs(x) > .94) x = Math.Sin(latitude - Math.Sign(latitude) * arc);
            else angle -= Math.Atan2(Math.Sin(arc), Math.Sqrt(1 - x * x) * Math.Cos(arc));
            double c = Math.Sqrt(1 - x * x);
            radial = new double3(x, c * Math.Cos(angle), c * Math.Sin(angle));
            return true;
        }

        static bool DayArrival(int world, double east, double north, double epoch)
        {
            if (!Capture(east, north, out var r)) return false;
            var light = SolarSystem.Surface(world, Math.Asin(r.x), Math.Atan2(r.z, r.y), 0, epoch + 70);
            return light.Direction.y > .1f && light.Visibility > .99f;
        }

        public void Tick(Expedition game, float dt)
        {
            var manifest = game.Freight;
            game.Route.Freight = manifest;
            if (manifest == null) return;
            bool changed = false;
            if (world != OceanWorld.World)
            {
                world = OceanWorld.World;
                clearings.Clear();
            }
            for (int slot = 0; slot < manifest.Capacity; slot++)
            {
                var job = manifest[slot];
                if (job == null) continue;
                bool drop = job.Destination == world;
                if (!drop && job.Origin != world) continue;
                var site = drop ? (job.DropEast, job.DropNorth, true) : (job.PickupEast, job.PickupNorth, false);
                if (clearings.Contains(site)) continue;
                clearings.Add(site);
                changed = true;
            }
            if (changed) LandingSite.UpdateFreight(this);
        }

        // Keep completed sites clear until departure. Restoring trees and rock
        // under a parked hull when the player collects payment would trap it.
        internal bool Clear(double east, double north, float radius)
        {
            if (world != OceanWorld.World) return false;
            foreach (var (x, z, landing) in clearings)
            {
                double dx = east - x, dz = Math.Abs(north - z);
                if (Math.Abs(dx) <= 6 + radius && dz <= 6 + radius) return true;
                if (landing && Math.Abs(dx + Apron) <= 19 + radius && dz <= 19 + radius) return true;
            }
            return false;
        }

        public void Dispose()
        {
            clearings.Clear();
            if (LandingSite.Freight == this) LandingSite.UpdateFreight(null);
        }
    }
}
