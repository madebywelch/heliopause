using System;
using UnityEngine;

namespace Heliopause
{
    public static class CrewCoordinates
    {
        public const int Capacity = 4;
        const float ViewRange = 2000;

        public static LandingSite Landing(uint seed, int slot) => LandingSite.ForCrew(seed, slot);

        public static float Distance(in CrewFrame a, in CrewFrame b) =>
            Translate(a, b, out var delta, out _) ? delta.magnitude : float.PositiveInfinity;

        // A frame's attitude takes its deck into the east/up/north axes at
        // that ship. Unity renders the local deck at the origin, unrotated.
        public static bool Relative(in CrewFrame local, in CrewFrame remote,
            out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!Translate(local, remote, out var delta, out var basis) ||
                delta.sqrMagnitude >= ViewRange * ViewRange ||
                !Valid(local.Rotation) || !Valid(remote.Rotation)) return false;

            var q = local.Rotation.normalized;
            var inverse = new Quaternion(-q.x, -q.y, -q.z, q.w);
            position = inverse * delta;
            rotation = (inverse * basis * remote.Rotation.normalized).normalized;
            return true;
        }

        // The same frame, looking at something that stands on the ground. Only
        // ships drop out of view with distance. Whoever walks far from theirs
        // is still beside someone, so callers limit the range from the eye.
        public static bool Relative(in CrewFrame local, in Place spot, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (local.World != spot.World || !Valid(local) || !Valid(local.Rotation) ||
                !Translate(Place.Of(local), spot, out var delta, out var basis)) return false;
            // Lift the spot off the curve and onto the flat ground this
            // machine draws. Beyond a sixth of the way round there is none.
            double climb = spot.Level - local.Altitude;
            double level = 1 - (climb - delta.y) / (OceanWorld.Radius + spot.Level);
            if (level < .5) return false;
            delta = new Vector3((float)(delta.x / level), (float)climb, (float)(delta.z / level));
            var q = local.Rotation.normalized;
            var inverse = new Quaternion(-q.x, -q.y, -q.z, q.w);
            position = inverse * delta;
            rotation = (inverse * basis).normalized;
            return true;
        }

        static bool Translate(in CrewFrame local, in CrewFrame remote, out Vector3 delta, out Quaternion basis)
        {
            delta = Vector3.zero;
            basis = Quaternion.identity;
            return local.World == remote.World && (uint)local.World < OceanWorld.WorldCount &&
                Valid(local) && Valid(remote) && Translate(Place.Of(local), Place.Of(remote), out delta, out basis);
        }

        // Length of a step north, as a share of the same step at the equator.
        // Near the ground every machine lays its terrain out in the plain east
        // and north metres of OceanWorld, where the lines of longitude never
        // close in. A friend placed on the sphere would stand on another hill.
        // Higher up ships fly round the sphere.
        internal static double Girth(double latitude, double level)
        {
            const double Low = ProximityFlight.ContactBand, High = OceanWorld.LocalRange;
            return 1 + Math.Clamp((level - Low) / (High - Low), 0, 1) * (Math.Cos(latitude) - 1);
        }

        internal static bool Translate(in Place local, in Place remote, out Vector3 delta, out Quaternion basis)
        {
            delta = Vector3.zero;
            basis = Quaternion.identity;
            if (local.World != remote.World) return false;

            // Retain the small height difference and curvature term separately.
            // Subtracting planet-sized floats loses contact-scale displacement.
            double latitude = remote.Latitude - local.Latitude;
            double longitude = Math.IEEERemainder(remote.Longitude - local.Longitude, 2 * Math.PI);
            double sl = Math.Sin(.5 * latitude), cl = Math.Cos(.5 * latitude);
            double so = Math.Sin(.5 * longitude), co = Math.Cos(.5 * longitude);
            double h = OceanWorld.Radius + remote.Level;
            double arc = 2 * Math.Cos(remote.Latitude) * so * so;
            delta = new Vector3(
                (float)(h * (2 * sl * cl + Math.Sin(local.Latitude) * arc)),
                (float)(remote.Level - local.Level - h * (2 * sl * sl + Math.Cos(local.Latitude) * arc)),
                (float)(h * Girth(remote.Latitude, remote.Level) * 2 * so * co));
            if (!float.IsFinite(delta.sqrMagnitude)) return false;

            // FlightScenery's tangent basis is Rx(longitude) Rz(-latitude).
            // Form localBasis^-1 * remoteBasis directly in half angles.
            double mean = .5 * (local.Latitude + remote.Latitude);
            basis = new Quaternion((float)(so * Math.Cos(mean)), (float)(so * Math.Sin(mean)),
                (float)(-co * sl), (float)(co * cl));
            return true;
        }

        internal static bool Valid(in CrewFrame frame) =>
            !frame.InTransfer && double.IsFinite(frame.Longitude) &&
            Math.Abs(frame.Latitude) <= .5 * Math.PI && frame.Altitude is >= Place.Floor and <= Place.Ceiling;

        static bool Valid(Quaternion rotation)
        {
            float norm = Quaternion.Dot(rotation, rotation);
            return float.IsFinite(norm) && norm > 1e-8f;
        }
    }

    public readonly partial struct LandingSite
    {
        // Every client surveys all four places, even if a pilot joins later.
        // If the first clearing is too isolated, all clients select the same
        // next clearing without changing the terrain or moving an existing ship.
        internal static LandingSite ForCrew(uint seed, int slot)
        {
            if ((uint)slot >= CrewCoordinates.Capacity) throw new ArgumentOutOfRangeException(nameof(slot));
            var sites = new LandingSite[CrewCoordinates.Capacity];
            for (int attempt = 0; attempt < 8; attempt++)
            {
                uint key = attempt == 0 ? seed : OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)seed), -attempt);
                sites[0] = SurveyHome(key);
                if (!sites[0].Valid || !SurveyGroup(sites, key)) continue;
                Reserve(sites);
                return Current = sites[slot];
            }
            throw new InvalidOperationException($"No safe crew landing on {OceanWorld.Name(OceanWorld.World)} for session {seed}.");
        }

        static bool SurveyGroup(LandingSite[] sites, uint seed)
        {
            // Allow a metre for elevation and longitude convergence when
            // testing the grid before taking the more expensive ground survey.
            const int spacing = OceanWorld.Spacing, separation = 41, range = 159;
            const float boarding = CrewParty.BoardingRange - 1;
            const int half = range / spacing, side = 2 * half + 1, cells = side * side;
            int first = (int)(OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)seed), 29) % cells);
            int occupied = 1;
            for (int i = 0; i < cells; i++)
            {
                // A stride coprime to the 79x79 square visits each grid point
                // once, with consecutive tests in different parts of the clearing.
                int cell = (first + 4019 * i) % cells;
                int dx = (cell % side - half) * spacing, dz = (cell / side - half) * spacing;
                if (dx * dx + dz * dz > range * range) continue;
                int x = (int)sites[0].East + dx, z = (int)sites[0].North + dz;
                if (NearEdge(x) || NearEdge(z)) continue;
                bool fits = true;
                for (int j = 0; j < occupied; j++)
                {
                    double a = x - sites[j].East, b = z - sites[j].North;
                    double d2 = a * a + b * b;
                    if (d2 < separation * separation || d2 > boarding * boarding) { fits = false; break; }
                }
                if (!fits) continue;
                float h = OceanWorld.Height(x, z);
                if (h < 2 || !Survey(x, z, h, out var site, out _)) continue;
                if (Mathf.Abs(site.Deck - sites[0].Deck) > 10) continue;
                if (!OceanWorld.TryLand(x+(Kestrel.Active?7.2:5.25), z-(Kestrel.Active?4.1:3.32), out _, out var ramp) || ramp.y < .965f) continue;
                sites[occupied++] = site;
                if (occupied == sites.Length) return true;
            }
            return false;
        }
    }
}
