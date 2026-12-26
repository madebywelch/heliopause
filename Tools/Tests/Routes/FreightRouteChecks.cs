using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Run in the runtime assembly of an isolated project to exercise the
    // same survey and control law that ship in the player.
    public static class FreightRouteChecks
    {
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Freight route " + reason);
        }

        public static void Validate()
        {
            int origin = OceanWorld.World;
            double epoch = BinarySystem.Time;
            try
            {
                const double radius = OceanWorld.Radius;
                var seam = FreightRoute.Offset(.47, Math.PI - 2 / radius, .47 * radius + 1, 3 - Math.PI * radius);
                Require((seam - new Vector2(1, 5)).magnitude < .001f, "lost metre precision at the date line");
                var air = new Squall();
                for (int world = 0; world < OceanWorld.WorldCount; world++)
                {
                    BinarySystem.Reset();
                    OceanWorld.World = BinarySystem.Next(world);
                    Require(FreightRoute.Survey(world, air, out double x, out double z), "no site on " + world);
                    Require(OceanWorld.World == BinarySystem.Next(world), "survey switched active world");
                    Require(FreightRoute.Survey(world, air, out double repeatX, out double repeatZ) &&
                        repeatX == x && repeatZ == z, "survey drifted");
                    var job = new Shipment { Origin = OceanWorld.World, Destination = world, DropEast = x, DropNorth = z };
                    Require(!FreightRoute.Insertion(job, world, out _), "uncollected job diverted warp");
                    job.Stage = FreightStage.Secured;
                    Require(!FreightRoute.Insertion(job, OceanWorld.World, out _), "wrong planet diverted warp");
                    Require(FreightRoute.Insertion(job, world, out var radial), "no daylight approach");
                    OceanWorld.World = world;
                    x -= FreightRoute.Apron;
                    Require(OceanWorld.TryLand(x, z, out float deck, out var ground) && ground.y > .99f,
                        "unsafe landing zone");
                    float low = float.PositiveInfinity, high = float.NegativeInfinity;
                    for (int i = -2; i <= 2; i += 2)
                    for (int j = -2; j <= 2; j += 2)
                    {
                        Require(OceanWorld.TryLand(job.DropEast + i, z + j, out float floor, out _), "wet terminal");
                        low = Mathf.Min(low, floor);
                        high = Mathf.Max(high, floor);
                    }
                    Require(high - low <= .25f, "terminal slope too steep");
                    var path = new Orbit(math.atan2(radial.z, radial.y), math.asin(radial.x), world);
                    var sun = SolarSystem.Surface(world, path.Latitude, path.Angle, 0, 190);
                    Require(sun.Direction.y > 0 && sun.Visibility > .99f, "survey failed to find daylight");
                    var aim = FreightRoute.Offset(path.Latitude, path.Angle, x, z);
                    Require(Mathf.Abs(aim.x) < .1f && Mathf.Abs(aim.y - 175000) < .1f, "capture missed approach");
                    Fly(path, x, z, deck);
                }
                BinarySystem.Reset();
                MixedCargo();
                // Vesper's eclipse used to invalidate the entire initial search sector.
                BinarySystem.Reset(43 * 7133.1);
                OceanWorld.World = 1;
                Require(FreightRoute.Survey(0, air, out _, out _), "no route around eclipse");
                Debug.Log("PASS freight surveys, landing sites and controlled descents on every world");
            }
            finally
            {
                OceanWorld.World = origin;
                BinarySystem.Reset(epoch);
            }
        }

        static void MixedCargo()
        {
            var jobs = new Shipment[3];
            for (int i = 0; i < jobs.Length; i++)
            {
                int world = i == 0 ? 1 : 3;
                var job = jobs[i] = CourierManifest.Offer(0, world, FreightKind.Dispatch);
                job.Slot = i;
                job.Id = (i + 1).ToString("x32");
                job.Stage = FreightStage.Secured;
                job.LoadedOnce = true;
                job.DropEast = 600000 + i * 10000;
                job.DropNorth = 810000;
                job.PickupEast = 10.2;
                job.PickupNorth = -4.1;
            }
            // Stowing Ochre last must not move a jump to Rime off the delivery course.
            var manifest = new CourierManifest();
            Require(manifest.Restore(jobs, 0, 3), "mixed freight setup");
            Jump(0, 3, 1);
            manifest.Select(2);
            Jump(0, 3, 2);
            Require(FreightRoute.ForWorld(manifest, 0) == null, "secured cargo routed back to source");
            jobs[0].Stage = FreightStage.Pickup;
            jobs[0].LoadedOnce = false;
            jobs[0].PickupNorth = Math.PI * OceanWorld.Radius - 1; // Night over the missed terminal.
            Require(manifest.Restore(jobs, 0, 3, 2), "missed pickup setup");
            Jump(3, 0, 0);

            void Jump(int origin, int target, int expected)
            {
                OceanWorld.World = origin;
                var up = math.normalize(BinarySystem.Separation(origin, target, BinarySystem.Time));
                var path = new Orbit(math.atan2(up.z, up.y), math.asin(up.x), origin);
                var route = new Transfer { Freight = manifest };
                int before = manifest.ActiveSlot;
                Require(route.Select(target), "select jump target");
                var blocked = new Orbit(math.atan2(-up.z, -up.y), math.asin(-up.x), origin);
                route.Observe(blocked, Vector2.zero);
                route.Observe(blocked, new Vector2(route.Error.x, -route.Error.y));
                Require(!route.Clear && !route.Begin(blocked, Quaternion.identity, 1), "warp through departure world");
                route.Observe(path, Vector2.zero);
                route.Observe(path, new Vector2(route.Error.x, -route.Error.y));
                Require(!route.Begin(path, Quaternion.identity, .1f) && manifest.ActiveSlot == before,
                    "preview or failed jump changed rack");
                Require(route.Begin(path, Quaternion.identity, 1) && manifest.ActiveSlot == expected, "wrong active rack");
                for (int i = 0; i < 360 && route.Active; i++)
                {
                    path = route.Advance(path, .25f);
                    var at = route.BarycentricPosition;
                    for (int planet = 0; planet < OceanWorld.WorldCount; planet++)
                        Require(math.distance(at, BinarySystem.Centre(planet, path.Epoch)) >
                            OceanWorld.Radius + Squall.TopFor(planet), "warp entered atmosphere");
                    Require(math.distance(at, SolarSystem.Centre(path.Epoch)) > SolarSystem.Radius, "warp entered star");
                }
                var job = manifest.Focus;
                bool pickup = job.Stage == FreightStage.Pickup;
                var aim = FreightRoute.Offset(path.Latitude, path.Angle, pickup ? job.PickupEast : job.DropEast - FreightRoute.Apron,
                    pickup ? job.PickupNorth : job.DropNorth);
                Require(path.World == target && Mathf.Abs(aim.x) < .1f && Mathf.Abs(aim.y - 175000) < .1f,
                    "wrong insertion for selected rack " + expected);
            }
        }

        // Follow rounded NAV cues twice a second, including a ten-second delay
        // after capture. Stop at the transition to the local collision solver.
        static void Fly(Orbit path, double x, double z, float deck)
        {
            const float dt = 1 / 30f;
            float yaw = 0, pitch = 0, power = .2f, desiredYaw = 0, desiredPitch = 0;
            for (int frame = 0; frame < 120 * 30 && path.Altitude > 420; frame++)
            {
                if (frame % 15 == 0)
                {
                    var aim = FreightRoute.Offset(path.Latitude, path.Angle, x, z);
                    desiredYaw = Mathf.Round(Mathf.Atan2(aim.x, aim.y) * Mathf.Rad2Deg);
                    desiredPitch = Mathf.Round(Mathf.Atan2((float)path.Altitude - deck, aim.magnitude) * Mathf.Rad2Deg);
                }
                if (frame >= 300)
                {
                    yaw = Mathf.MoveTowardsAngle(yaw, desiredYaw, 25 * dt);
                    pitch = Mathf.MoveTowards(pitch, desiredPitch, 25 * dt);
                    if (pitch > 30) power = Mathf.MoveTowards(power, 1, .32f * dt);
                }
                var input = Vector3.forward * Mathf.InverseLerp(.2f, 1, power);
                yaw += ProximityFlight.Fly(path, Quaternion.Euler(pitch, yaw, 0), input, power, false, dt);
            }
            var remaining = FreightRoute.Offset(path.Latitude, path.Angle, x, z);
            Require(path.Altitude <= 420 && remaining.magnitude < 600 && path.Speed < 150,
                "failed to reach final approach on " + path.World);
        }
    }
}
