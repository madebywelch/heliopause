using System;
using Unity.Mathematics;
using UnityEngine;

// Only the disposable freight fixture compiles this into the runtime assembly.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]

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

        // A satellite is entered southbound.
        static int Bound(int world) => OceanWorld.Parent(world) < 0 ? 1 : -1;

        public static void Validate()
        {
            int origin = OceanWorld.World;
            double epoch = BinarySystem.Time;
            try
            {
                double radius = OceanWorld.Radius;
                var seam = FreightRoute.Offset(OceanWorld.World, .47, Math.PI - 2 / radius, .47 * radius + 1, 3 - Math.PI * radius);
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
                    var aim = FreightRoute.Offset(path.World, path.Latitude, path.Angle, x, z);
                    Require(Mathf.Abs(aim.x) < .1f && Math.Abs(aim.y - Bound(world) * FreightRoute.LeadOn(world)) < .1f, "capture missed approach");
                    Fly(path, x, z, deck);
                }
                BinarySystem.Reset();
                MixedCargo();
                ValidateOrbitalWarp();
                // An eclipse at the foot of the star's light once invalidated the
                // entire initial search sector.
                double shaded = 0;
                while (SolarSystem.At(BinarySystem.Centre(0, shaded) + 1.0001 * OceanWorld.RadiusOf(0) *
                    math.normalize(SolarSystem.Centre(shaded) - BinarySystem.Centre(0, shaded)), shaded).Visibility > 0) shaded += 60;
                BinarySystem.Reset(shaded);
                OceanWorld.World = 1;
                Require(FreightRoute.Survey(0, air, out _, out _), "no route around eclipse");
                // Lumen hides the star from all of Rime for over an hour, and
                // Vesper hides it from Cinder. Orders are taken all the same.
                foreach (int world in new[] { 3, 4 })
                {
                    shaded = 0;
                    while (SolarSystem.AtWorld(world, shaded).Visibility > 0 || SolarSystem.AtWorld(world, shaded + 1500).Visibility > 0) shaded += 300;
                    BinarySystem.Reset(shaded + 600);
                    Require(FreightRoute.Survey(world, air, out double x, out double z) && OceanWorld.TryLand(world, x, z, out _, out _),
                        "no depot in the shadow of the neighbour of " + world);
                }
                Debug.Log("PASS freight surveys, landing sites and controlled descents on every world");
            }
            finally
            {
                OceanWorld.World = origin;
                BinarySystem.Reset(epoch);
            }
        }

        public static void ValidateOrbitalWarp()
        {
            int previous = OceanWorld.World;
            try
            {
                for (int world = 0; world < OceanWorld.WorldCount; world++)
                {
                    OceanWorld.World = world;
                    double radius = OceanWorld.Radius;
                    double lead = FreightRoute.LeadOn(world);
                    int other = BinarySystem.Next(world);
                    CheckCoast(world, other);
                    // A quarter of the way home the moon has let go already.
                    OceanWorld.World = world;
                    bool pickup = world % 2 == 0;
                    var job = CourierManifest.CargoFixture.Sample(pickup ? world : other, pickup ? other : world, FreightKind.Dispatch);
                    job.Id = (world + 1).ToString("x32");
                    job.LoadedOnce = !pickup;
                    job.Stage = pickup ? FreightStage.Pickup : FreightStage.Secured;
                    job.PickupApron = true;
                    job.PickupEast = job.DropEast = FreightRoute.Apron;
                    job.PickupNorth = Math.PI * OceanWorld.RadiusOf(job.Origin);
                    job.DropNorth = Math.PI * OceanWorld.RadiusOf(job.Destination);
                    var ledger = new CourierManifest();
                    Require(ledger.Restore(new[] { job }, 100), "local warp manifest rejected");
                    var route = new Transfer { Freight = ledger };
                    Require(route.Select(world), "local depot unavailable");
                    var near = new Orbit(Math.PI - (lead * 12 / 7 - 1) / radius);
                    route.Observe(near, Vector2.zero);
                    Require(!route.OrbitalHop && !route.Begin(near, Quaternion.identity) &&
                        route.TargetWorld == world, "near depot skipped by warp");

                    // Include the antipode, a westbound crossing of the seam,
                    // an oblique approach and both sides of the capture shell.
                    var path = new Orbit();
                    path.Follow(new CrewFrame { World = world, Latitude = world == 2 ? .8 : 0,
                        Longitude = world == 0 ? 0 : -2, Epoch = BinarySystem.Time,
                        Velocity = world == 0 ? Vector3.zero : Vector3.forward * 5891.5f,
                        Altitude = world == 1 ? Squall.TopFor(world) + 100 : world == 3 ? 210000 : ProximityFlight.OrbitHeight });
                    void Engage()
                    {
                        route.Observe(path, Vector2.zero);
                        Require(route.OrbitalHop && route.Clear && Math.Abs(route.Target.y) < .001, "incorrect orbit bearing");
                        route.Observe(path, new Vector2(route.Error.x, -route.Error.y));
                        var facing = Quaternion.LookRotation(route.Target);
                        Require(route.Begin(path, facing), "orbital ignition");
                        Require(math.distance(path.BarycentricPosition, route.BarycentricPosition) < .01,
                            "orbital warp jumped at departure");
                    }
                    Engage();
                    path = route.Advance(path, route.SecondsLeft * .4f);
                    var frame = new CrewFrame { World = world, Orbit = true, Warp = 1, Latitude = path.Latitude,
                        Longitude = path.Angle, Altitude = path.Altitude, Epoch = path.Epoch,
                        Facing = Quaternion.identity, Rotation = route.Orientation, Velocity = path.LocalVelocity,
                        Air = new ShipAir.State { Present = true }, Water = WaterState.Full };
                    route.CapturePassage(ref frame);
                    Require(CrewFrame.Valid(frame), "orbital cruise rejected for passenger");
                    var passenger = new Transfer();
                    var passengerPath = new Orbit();
                    passengerPath.Follow(frame);
                    passenger.Follow(frame, passengerPath);
                    var position = route.BarycentricPosition;
                    Require(passenger.OrbitalHop && math.distance(position, passenger.BarycentricPosition) < .01 &&
                        Math.Abs(passenger.SpeedKm - route.SpeedKm) < .001f,
                        "passenger diverged from orbital path");
                    path = route.Drop(path);
                    Require(!route.Active && path.World == world && path.OrbitSafe &&
                        math.distance(position, path.BarycentricPosition) < .01 && route.TargetWorld == world,
                        "orbital dropout left local route or displaced ship");
                    Engage();
                    double last = double.PositiveInfinity;
                    var site = Orbit.Radial(0, Math.PI);
                    for (int i = 0; route.Active && i < 500; i++)
                    {
                        path = route.SecondsLeft <= .06f ? Capture(route, path) : route.Advance(path, .05f);
                        var v = route.BarycentricPosition - BinarySystem.Centre(world, path.Epoch);
                        double distance = radius * math.acos(math.clamp(math.dot(math.normalize(v), site), -1, 1));
                        Require(math.length(v) > radius + Squall.TopFor(world) && distance <= last + .01,
                            "orbital warp crossed terrain or passed the depot");
                        last = distance;
                    }
                    var bearing = Vector3.ProjectOnPlane(path.Local(site), Vector3.up).normalized;
                    Require(!route.Active && path.World == world && path.OrbitSafe && Math.Abs(last - lead) < .01 &&
                        Vector3.Dot(path.LocalVelocity.normalized, bearing) > .999f &&
                        Vector3.Dot(route.Course, path.LocalVelocity.normalized) > .999f,
                        "orbital capture failed to line up a manual descent");
                    route.Observe(path, Vector2.zero);
                    Require(!route.OrbitalHop && route.TargetWorld == world && ledger.Focus.Stage == job.Stage,
                        "arrival skipped freight stage or rearmed warp");
                }
                Debug.Log("PASS local cargo orbital warp, drop, passenger replay and final approach on every world");
            }
            finally { OceanWorld.World = previous; }
        }

        static void CheckCoast(int world, int other)
        {
            var up = math.normalize(BinarySystem.Separation(world, other, BinarySystem.Time));
            var path = new Orbit();
            path.Follow(new CrewFrame { World = world, Latitude = math.asin(up.x), Longitude = math.atan2(up.z, up.y),
                Altitude = 120000, Epoch = BinarySystem.Time, Velocity = Vector3.up * 5891.5f });
            var route = new Transfer();
            Require(route.Select(other), "deep cruise destination");
            route.Observe(path, Vector2.zero);
            route.Observe(path, new Vector2(route.Error.x, -route.Error.y));
            Require(route.Begin(path, Quaternion.LookRotation(route.Target)) &&
                Math.Abs(route.SpeedKm * 1000 - path.Speed) < .01, "warp lost departure speed");
            Require(VerifyDrift(path) < path.Speed, "gravity stopped affecting the outbound climb");
            path = route.Advance(path, route.SecondsLeft * .25f);
            path = route.Drop(path);
            Require(route.InTransitSpace && Math.Abs(path.Speed - 5891.5) < .01 &&
                Vector3.Dot(path.LocalVelocity.normalized, route.Course) > .999f, "manual exit lost cruise momentum");
            VerifyDrift(path);

            static double VerifyDrift(Orbit start)
            {
                const float dt = 1f / 30;
                var gravity = start.Preview();
                var neutral = start.Preview();
                var off = start.Preview();
                for (int i = 0; i < 900; i++)
                {
                    gravity.Advance(dt);
                    ProximityFlight.Fly(neutral, Quaternion.identity, Vector3.zero, ProximityFlight.Unlimited, false, dt);
                    ProximityFlight.Fly(off, Quaternion.identity, Vector3.zero, 0, false, dt);
                }
                foreach (var ship in new[] { neutral, off })
                    Require(math.distance(ship.BarycentricPosition, gravity.BarycentricPosition) < .01 &&
                        math.distance(ship.BarycentricVelocity, gravity.BarycentricVelocity) < .001,
                        $"uncommanded force while coasting from {start.Altitude:F0} m");
                return gravity.Speed;
            }
        }

        // Sample the last 10 ms in the destination frame. Check displacement
        // as well as the instrument so a cosmetic speed fade cannot pass.
        static Orbit Capture(Transfer route, Orbit path)
        {
            path = route.Advance(path, route.SecondsLeft - .01f);
            var from = route.BarycentricPosition - BinarySystem.Centre(route.TargetWorld, path.Epoch);
            float speed = route.SpeedKm * 1000;
            float dt = route.SecondsLeft;
            path = route.Advance(path, dt);
            double measured = math.distance(from, path.RelativePosition) / dt;
            // Capture is faster over a heavier world, and so is the last brake.
            double slack = Math.Max(3, .002 * path.Speed);
            Require(!route.Active && Math.Abs(speed - path.Speed) < slack && Math.Abs(measured - path.Speed) < slack,
                $"capture discontinuity on {path.World}, indicated {speed:F1}, travelled {measured:F1}, exit {path.Speed:F1} m/s");
            return path;
        }

        static void MixedCargo()
        {
            var jobs = new Shipment[3];
            for (int i = 0; i < jobs.Length; i++)
            {
                int world = i == 0 ? 1 : 3;
                var job = jobs[i] = CourierManifest.CargoFixture.Sample(0, world, FreightKind.Dispatch);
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
            Require(manifest.Restore(jobs, 0), "mixed freight setup");
            Jump(0, 3, 1);
            manifest.Select(2);
            Jump(0, 3, 2);
            Require(FreightRoute.ForWorld(manifest, 0) == null, "secured cargo routed back to source");
            jobs[0].Stage = FreightStage.Pickup;
            jobs[0].LoadedOnce = false;
            jobs[0].PickupNorth = Math.PI * OceanWorld.RadiusOf(0) - 1; // Night over the missed terminal.
            Require(manifest.Restore(jobs, 0, 2), "missed pickup setup");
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
                Require(!route.Clear && !route.Begin(blocked, Quaternion.identity), "warp through departure world");
                route.Observe(path, Vector2.zero);
                route.Observe(path, new Vector2(route.Error.x, -route.Error.y));
                Require(manifest.ActiveSlot == before, "preview changed rack");
                Require(route.Begin(path, Quaternion.identity) && manifest.ActiveSlot == expected, "wrong active rack");
                for (int i = 0; i < 360 && route.Active; i++)
                {
                    path = route.SecondsLeft <= .26f ? Capture(route, path) : route.Advance(path, .25f);
                    var at = route.BarycentricPosition;
                    for (int planet = 0; planet < OceanWorld.WorldCount; planet++)
                        Require(math.distance(at, BinarySystem.Centre(planet, path.Epoch)) >
                            OceanWorld.RadiusOf(planet) + Squall.TopFor(planet), "warp entered atmosphere");
                    Require(math.distance(at, SolarSystem.Centre(path.Epoch)) > SolarSystem.Radius, "warp entered star");
                }
                var job = manifest.Focus;
                bool pickup = job.Stage == FreightStage.Pickup;
                var aim = FreightRoute.Offset(path.World, path.Latitude, path.Angle, pickup ? job.PickupEast : job.DropEast - FreightRoute.Apron,
                    pickup ? job.PickupNorth : job.DropNorth);
                Require(path.World == target && Mathf.Abs(aim.x) < .1f && Math.Abs(aim.y - Bound(target) * FreightRoute.LeadOn(target)) < .1f,
                    "wrong insertion for selected rack " + expected);
            }
        }

        // Follow rounded NAV cues twice a second, including a ten-second delay
        // after capture. Stop at the transition to the local collision solver.
        static void Fly(Orbit path, double x, double z, float deck)
        {
            const float dt = 1 / 30f;
            float contact = OceanWorld.ContactHeight;
            float yaw = 0, pitch = 0, desiredYaw = 0, desiredPitch = 0;
            bool air = OceanWorld.HasAir(path.World), under = false;
            for (int frame = 0; frame < 120 * 30 && path.Altitude > contact; frame++)
            {
                if (frame % 15 == 0)
                {
                    var aim = FreightRoute.Offset(path.World, path.Latitude, path.Angle, x, z);
                    desiredYaw = Mathf.Round(Mathf.Atan2(aim.x, aim.y) * Mathf.Rad2Deg);
                    // In vacuum aim above the apron until the speed limit comes down,
                    // then turn onto the steeper final descent.
                    float height = (float)path.Altitude - deck;
                    if (!air && path.Altitude > 5200) height -= 500;
                    desiredPitch = Mathf.Round(Mathf.Atan2(height, aim.magnitude) * Mathf.Rad2Deg);
                }
                if (frame >= 300)
                {
                    yaw = Mathf.MoveTowardsAngle(yaw, desiredYaw, 25 * dt);
                    pitch = Mathf.MoveTowards(pitch, desiredPitch, 25 * dt);
                }
                // An open limit would carry the ship through final approach at
                // impact speed. Wind it down to 120 m/s at the 5 km mark.
                // Without air nothing turns the course or slows the ship. Keep W
                // down behind the marker and hold H over the last stretch.
                under = pitch > 30 || !air && under;
                var input = under ? Vector3.forward : Vector3.zero;
                float left = (float)Math.Sqrt(Math.Pow(path.Altitude - deck, 2) +
                    FreightRoute.Offset(path.World, path.Latitude, path.Angle, x, z).sqrMagnitude);
                bool brake = !air && path.Speed > 140 &&
                    left < 1.4f * ProximityFlight.BrakeDistance((float)path.Speed) + 900;
                yaw += ProximityFlight.Fly(path, Quaternion.Euler(pitch, yaw, 0), brake ? Vector3.zero : input,
                    path.Altitude <= 5200 ? 120 : ProximityFlight.Unlimited, brake, dt);
            }
            var remaining = FreightRoute.Offset(path.World, path.Latitude, path.Angle, x, z);
            // At handoff the airless approach should be at least 30 degrees steep.
            float reach = air ? 600 : 1.8f * (contact - deck);
            Require(path.Altitude <= contact && remaining.magnitude < reach && path.Speed < 45 + .25f * contact,
                $"final approach on {path.World}, altitude {path.Altitude:F1} m, offset {remaining.magnitude:F1} m, speed {path.Speed:F1} m/s");
        }
    }
}
